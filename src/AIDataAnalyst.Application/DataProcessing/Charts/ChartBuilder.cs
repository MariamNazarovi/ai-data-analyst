using System.Globalization;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.DataProcessing.Charts;

/// <summary>
/// Chooses which charts to show for a dataset and fills them with pre-aggregated data.
/// </summary>
/// <remarks>
/// Selection follows the column roles, which is how a competent analyst would pick them too: one
/// numeric column suggests a histogram, one categorical column a frequency bar chart, a categorical
/// and a numeric column a comparison, a date column a trend line, and several numeric columns a
/// correlation heatmap. Charts are then ranked so the most informative appear first, because a wide
/// dataset can support far more charts than anyone wants to scroll through.
///
/// No part of this involves a language model, and nothing executable ever crosses the wire — the
/// backend emits a chart type from a fixed enum plus its data points, and the frontend decides how
/// to draw them.
/// </remarks>
public sealed class ChartBuilder : IChartBuilder
{
    private readonly DataProcessingOptions _options;

    public ChartBuilder(IOptions<DataProcessingOptions> options)
        : this(options.Value)
    {
    }

    public ChartBuilder(DataProcessingOptions options)
    {
        _options = options;
    }

    public IReadOnlyList<ChartDefinition> BuildFromProfile(DatasetProfile profile)
    {
        var charts = new List<ChartDefinition>();

        charts.AddRange(BuildNumericDistributions(profile));
        charts.AddRange(BuildCategoricalFrequencies(profile));
        charts.AddRange(BuildTemporalTrends(profile));
        charts.AddRange(BuildNumericBoxPlots(profile));

        var heatmap = BuildCorrelationHeatmap(profile);

        if (heatmap is not null)
        {
            charts.Add(heatmap);
        }

        return charts
            .OrderBy(c => c.Priority)
            .ThenBy(c => c.Title, StringComparer.Ordinal)
            .Take(_options.MaxRecommendedCharts)
            .ToArray();
    }

    /// <summary>
    /// Histograms for numeric columns, most-varied first. A column whose values barely move tells
    /// the reader nothing, so it sorts below one with a real spread.
    /// </summary>
    private static IEnumerable<ChartDefinition> BuildNumericDistributions(DatasetProfile profile)
    {
        var numericColumns = profile.Columns
            .Where(c => c.Role == ColumnRole.Numeric && c.Numeric is { Count: > 0 })
            .OrderByDescending(c => c.Numeric!.CoefficientOfVariation ?? 0)
            .Take(4);

        foreach (var column in numericColumns)
        {
            var stats = column.Numeric!;

            if (stats.Histogram.Count == 0)
            {
                continue;
            }

            yield return new ChartDefinition
            {
                Id = $"histogram-{column.SqlName}",
                Type = ChartType.Histogram,
                Title = $"Distribution of {column.Name}",
                Subtitle = FormattableString.Invariant(
                    $"mean {Format(stats.Mean)} · median {Format(stats.Median)} · sd {Format(stats.StandardDeviation)}"),
                Rationale =
                    $"{column.Name} is numeric, so a histogram shows where its values concentrate and whether the " +
                    "distribution is skewed.",
                Priority = 10,
                XAxisLabel = column.Name,
                YAxisLabel = "Rows",
                SourceColumns = new[] { column.Name },
                Points = stats.Histogram
                    .Select(bin => new ChartPoint { Label = bin.Label, Y = bin.Count })
                    .ToArray()
            };
        }
    }

    /// <summary>
    /// Frequency charts for categorical columns. Horizontal bars once the labels get long, because
    /// vertical labels become unreadable at an angle.
    /// </summary>
    private static IEnumerable<ChartDefinition> BuildCategoricalFrequencies(DatasetProfile profile)
    {
        var categoricalColumns = profile.Columns
            .Where(c => c.Role is ColumnRole.Categorical or ColumnRole.Boolean)
            .Where(c => c.Categorical is { TopValues.Count: > 0 })
            .OrderByDescending(c => c.Categorical!.NormalisedEntropy)
            .Take(4);

        foreach (var column in categoricalColumns)
        {
            var stats = column.Categorical!;
            var longLabels = stats.TopValues.Any(v => v.Value.Length > 14);

            // A pie only reads well as part-to-whole with three to six slices. Two slices is a
            // single ratio better shown as bars, and past six the slices blur together.
            var isSmallSet = stats.UniqueCount is >= 3 and <= 6;

            yield return new ChartDefinition
            {
                Id = $"frequency-{column.SqlName}",
                Type = isSmallSet ? ChartType.Pie : longLabels ? ChartType.HorizontalBar : ChartType.Bar,
                Title = $"{column.Name} by frequency",
                Subtitle = $"{stats.UniqueCount:N0} distinct value(s)",
                Rationale =
                    $"{column.Name} groups rows into a small number of categories, so a frequency chart shows how " +
                    "the data is split between them.",
                Priority = 20,
                XAxisLabel = column.Name,
                YAxisLabel = "Rows",
                SourceColumns = new[] { column.Name },
                Points = stats.TopValues
                    .Take(12)
                    .Select(v => new ChartPoint { Label = Truncate(v.Value), Y = v.Count })
                    .ToArray(),
                IsSampled = stats.UniqueCount > stats.TopValues.Count
            };
        }
    }

    /// <summary>Row volume over time for each date column, at a granularity that stays readable.</summary>
    private static IEnumerable<ChartDefinition> BuildTemporalTrends(DatasetProfile profile)
    {
        var temporalColumns = profile.Columns
            .Where(c => c.Role == ColumnRole.Temporal && c.Temporal is { Timeline.Count: > 1 })
            .Take(2);

        foreach (var column in temporalColumns)
        {
            var stats = column.Temporal!;

            yield return new ChartDefinition
            {
                Id = $"trend-{column.SqlName}",
                Type = ChartType.Line,
                Title = $"Records over time by {column.Name}",
                Subtitle = FormattableString.Invariant(
                    $"{stats.Min:yyyy-MM-dd} to {stats.Max:yyyy-MM-dd}, grouped by {stats.Granularity}"),
                Rationale =
                    $"{column.Name} is a date, so plotting row counts against it shows coverage over the period and " +
                    "any gaps or spikes.",
                Priority = 5,
                XAxisLabel = column.Name,
                YAxisLabel = "Rows",
                SourceColumns = new[] { column.Name },
                Points = stats.Timeline
                    .Select(b => new ChartPoint { Label = b.Label, Y = b.Count })
                    .ToArray()
            };
        }
    }

    /// <summary>
    /// A single box plot comparing the spread of several numeric columns.
    /// </summary>
    /// <remarks>
    /// Only produced when the columns share a comparable magnitude. Putting a unit price and an
    /// annual revenue on the same axis renders one box as a flat line and communicates nothing.
    /// </remarks>
    private static IEnumerable<ChartDefinition> BuildNumericBoxPlots(DatasetProfile profile)
    {
        var candidates = profile.Columns
            .Where(c => c.Role == ColumnRole.Numeric && c.Numeric is { Count: > 4 })
            .ToArray();

        if (candidates.Length < 2)
        {
            yield break;
        }

        var comparable = GroupByMagnitude(candidates).FirstOrDefault(g => g.Count >= 2);

        if (comparable is null)
        {
            yield break;
        }

        yield return new ChartDefinition
        {
            Id = "boxplot-numeric",
            Type = ChartType.BoxPlot,
            Title = "Spread and outliers by column",
            Subtitle = "Whiskers span 1.5 × IQR; points beyond them are flagged as outliers",
            Rationale =
                "These numeric columns share a similar scale, so a box plot compares their spread and shows where " +
                "outliers sit relative to the bulk of the data.",
            Priority = 30,
            YAxisLabel = "Value",
            SourceColumns = comparable.Select(c => c.Name).ToArray(),
            Points = Array.Empty<ChartPoint>(),
            BoxPlots = comparable.Select(BuildBox).ToArray()
        };
    }

    private static BoxPlotSeries BuildBox(ColumnProfile column)
    {
        var stats = column.Numeric!;
        var outliers = column.Outliers;

        var lowerFence = outliers?.LowerFence ?? stats.Min;
        var upperFence = outliers?.UpperFence ?? stats.Max;

        return new BoxPlotSeries
        {
            Label = column.Name,
            Minimum = Math.Max(stats.Min, lowerFence),
            Q1 = stats.Q1,
            Median = stats.Median,
            Q3 = stats.Q3,
            Maximum = Math.Min(stats.Max, upperFence),
            Count = stats.Count,
            Outliers = outliers?.ExampleValues ?? Array.Empty<double>()
        };
    }

    /// <summary>
    /// Buckets numeric columns by order of magnitude of their median, so only columns that would
    /// actually be legible on a shared axis are plotted together.
    /// </summary>
    private static IReadOnlyList<List<ColumnProfile>> GroupByMagnitude(IReadOnlyList<ColumnProfile> columns)
    {
        var groups = new Dictionary<int, List<ColumnProfile>>();

        foreach (var column in columns)
        {
            var median = Math.Abs(column.Numeric!.Median);
            var magnitude = median < 1 ? 0 : (int)Math.Floor(Math.Log10(median));

            if (!groups.TryGetValue(magnitude, out var bucket))
            {
                bucket = new List<ColumnProfile>();
                groups[magnitude] = bucket;
            }

            bucket.Add(column);
        }

        return groups.Values.OrderByDescending(g => g.Count).ToArray();
    }

    private static ChartDefinition? BuildCorrelationHeatmap(DatasetProfile profile)
    {
        var correlations = profile.Correlations;

        if (correlations.IsEmpty || correlations.Values.Count == 0)
        {
            return null;
        }

        return new ChartDefinition
        {
            Id = "correlation-heatmap",
            Type = ChartType.Heatmap,
            Title = "Correlation between numeric columns",
            Subtitle = "Pearson coefficient, -1 to 1",
            Rationale =
                "With several numeric columns, a heatmap shows every pairwise linear relationship at once. " +
                "Correlation is not causation.",
            Priority = 15,
            SourceColumns = correlations.Columns,
            Points = Array.Empty<ChartPoint>(),
            Heatmap = new HeatmapData
            {
                XLabels = correlations.Columns,
                YLabels = correlations.Columns,
                Values = correlations.Values,
                MinValue = -1,
                MaxValue = 1
            }
        };
    }

    private static string Format(double value) =>
        Math.Abs(value) >= 1000
            ? value.ToString("N0", CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Truncate(string value, int max = 24) =>
        value.Length <= max ? value : value[..max] + "…";
}
