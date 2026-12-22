using System.Globalization;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIDataAnalyst.Application.Services;

/// <summary>Produces the full set of recommended charts for a dataset.</summary>
public interface IChartService
{
    Task<IReadOnlyList<ChartDefinition>> GetChartsAsync(
        Guid datasetId,
        DatasetProfile profile,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Combines the charts derivable from the stored profile with the ones that need a query.
/// </summary>
/// <remarks>
/// <para>
/// The profile answers questions about one column at a time — its distribution, its categories, its
/// coverage over time. Relationships between columns need the rows: revenue per category, revenue
/// over time, one measure against another. Those three are built here by running a query against the
/// dataset sandbox.
/// </para>
/// <para>
/// The grouped and time-series charts are expressed as <see cref="AnalysisPlan"/>s and compiled by
/// the same compiler the chat uses, so they get the same guarantees — quoted identifiers, bound
/// parameters, a row cap — with no second SQL-building code path to keep safe.
/// </para>
/// <para>
/// A chart that fails to build is skipped and logged, never allowed to fail the whole response: one
/// bad column should cost the user one chart, not the dashboard.
/// </para>
/// </remarks>
public sealed class ChartService : IChartService
{
    private const int MaxGroups = 12;
    private const int MaxGroupingCardinality = 20;

    private readonly IChartBuilder _profileCharts;
    private readonly IDatasetSandboxReader _sandbox;
    private readonly IAnalysisPlanCompiler _compiler;
    private readonly DataProcessingOptions _options;
    private readonly ILogger<ChartService> _logger;

    public ChartService(
        IChartBuilder profileCharts,
        IDatasetSandboxReader sandbox,
        IAnalysisPlanCompiler compiler,
        IOptions<DataProcessingOptions> options,
        ILogger<ChartService> logger)
    {
        _profileCharts = profileCharts;
        _sandbox = sandbox;
        _compiler = compiler;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ChartDefinition>> GetChartsAsync(
        Guid datasetId,
        DatasetProfile profile,
        CancellationToken cancellationToken = default)
    {
        var charts = _profileCharts.BuildFromProfile(profile).ToList();

        var measure = SelectMeasure(profile);
        var grouping = SelectGrouping(profile);
        var temporal = profile.Columns.FirstOrDefault(c => c.Temporal is { Timeline.Count: > 1 });

        if (measure is not null && temporal is not null)
        {
            await TryAddAsync(charts, () => BuildMeasureOverTimeAsync(datasetId, measure, temporal, cancellationToken));
        }

        if (measure is not null && grouping is not null)
        {
            await TryAddAsync(charts, () => BuildMeasureByGroupAsync(datasetId, measure, grouping, cancellationToken));
        }

        await TryAddAsync(charts, () => BuildScatterAsync(datasetId, profile, cancellationToken));

        return charts
            .OrderBy(c => c.Priority)
            .ThenBy(c => c.Title, StringComparer.Ordinal)
            .Take(_options.MaxRecommendedCharts)
            .ToArray();
    }

    /// <summary>
    /// A measure summed over time — the chart people usually mean by "the trend", as opposed to the
    /// profile's count of rows per period.
    /// </summary>
    private async Task<ChartDefinition?> BuildMeasureOverTimeAsync(
        Guid datasetId,
        ColumnProfile measure,
        ColumnProfile temporal,
        CancellationToken cancellationToken)
    {
        var granularity = temporal.Temporal!.Granularity;

        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.Trend,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = measure.Name,
            TimeColumn = temporal.Name,
            TimeGranularity = granularity
        };

        var result = await RunPlanAsync(datasetId, plan, cancellationToken);

        if (result is null || result.RowCount < 2)
        {
            return null;
        }

        return new ChartDefinition
        {
            Id = $"trend-{measure.SqlName}-{temporal.SqlName}",
            Type = ChartType.Line,
            Title = $"Total {measure.Name} over time",
            Subtitle = $"Summed by {granularity} of {temporal.Name}",
            Rationale =
                $"{temporal.Name} is a date and {measure.Name} is a measure, so a line shows how the total " +
                "moves across the period.",
            Priority = 3,
            XAxisLabel = temporal.Name,
            YAxisLabel = measure.Name,
            SourceColumns = new[] { temporal.Name, measure.Name },
            Points = result.Rows
                .Where(r => r[0] is not null)
                .Select(r => new ChartPoint { Label = Convert.ToString(r[0], CultureInfo.InvariantCulture), Y = ToDouble(r[1]) })
                .ToArray()
        };
    }

    private async Task<ChartDefinition?> BuildMeasureByGroupAsync(
        Guid datasetId,
        ColumnProfile measure,
        ColumnProfile grouping,
        CancellationToken cancellationToken)
    {
        var plan = new AnalysisPlan
        {
            Intent = PlanIntents.TopN,
            Aggregation = PlanAggregations.Sum,
            TargetColumn = measure.Name,
            GroupByColumn = grouping.Name,
            Limit = MaxGroups,
            Descending = true
        };

        var result = await RunPlanAsync(datasetId, plan, cancellationToken);

        if (result is null || result.RowCount < 2)
        {
            return null;
        }

        var points = result.Rows
            .Select(r => new ChartPoint
            {
                Label = Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? "(missing)",
                Y = ToDouble(r[1])
            })
            .ToArray();

        return new ChartDefinition
        {
            Id = $"by-group-{measure.SqlName}-{grouping.SqlName}",
            Type = points.Any(p => p.Label!.Length > 14) ? ChartType.HorizontalBar : ChartType.Bar,
            Title = $"Total {measure.Name} by {grouping.Name}",
            Subtitle = grouping.UniqueCount > MaxGroups ? $"Top {MaxGroups} of {grouping.UniqueCount}" : null,
            Rationale =
                $"{grouping.Name} is categorical and {measure.Name} is a measure, so a bar chart compares the " +
                "totals across groups.",
            Priority = 7,
            XAxisLabel = grouping.Name,
            YAxisLabel = $"Total {measure.Name}",
            SourceColumns = new[] { grouping.Name, measure.Name },
            Points = points,
            IsSampled = grouping.UniqueCount > MaxGroups
        };
    }

    /// <summary>
    /// A scatter plot of the most strongly correlated pair of numeric columns, sampled so the payload
    /// stays small however large the dataset is.
    /// </summary>
    private async Task<ChartDefinition?> BuildScatterAsync(
        Guid datasetId,
        DatasetProfile profile,
        CancellationToken cancellationToken)
    {
        var pair = profile.Correlations.AllPairs.FirstOrDefault();

        if (pair is null)
        {
            return null;
        }

        var points = await _sandbox.SamplePairsAsync(
            datasetId,
            pair.ColumnA,
            pair.ColumnB,
            _options.MaxScatterPoints,
            cancellationToken);

        if (points.Count < 3)
        {
            return null;
        }

        return new ChartDefinition
        {
            Id = $"scatter-{pair.ColumnA}-{pair.ColumnB}".ToLowerInvariant().Replace(' ', '-'),
            Type = ChartType.Scatter,
            Title = $"{pair.ColumnB} against {pair.ColumnA}",
            Subtitle = FormattableString.Invariant(
                $"r = {pair.Coefficient:0.###} ({pair.Strength} {pair.Direction})"),
            Rationale =
                "These are the two most strongly correlated numeric columns. A scatter plot shows whether the " +
                "relationship is genuinely linear or driven by a few points. Correlation is not causation.",
            Priority = 12,
            XAxisLabel = pair.ColumnA,
            YAxisLabel = pair.ColumnB,
            SourceColumns = new[] { pair.ColumnA, pair.ColumnB },
            Points = points.Select(p => new ChartPoint { X = p.X, Y = p.Y }).ToArray(),
            IsSampled = points.Count < pair.SampleSize
        };
    }

    private async Task<QueryResult?> RunPlanAsync(Guid datasetId, AnalysisPlan plan, CancellationToken cancellationToken)
    {
        var schema = await _sandbox.GetSchemaAsync(datasetId, cancellationToken);
        var validation = _compiler.Validate(plan, schema);

        if (!validation.IsValid)
        {
            _logger.LogDebug("Skipping a query-backed chart: {Reason}", validation.Error);
            return null;
        }

        var compiled = _compiler.Compile(plan, schema);

        return await _sandbox.ExecuteQueryAsync(datasetId, compiled.Sql, compiled.Parameters, cancellationToken);
    }

    private async Task TryAddAsync(List<ChartDefinition> charts, Func<Task<ChartDefinition?>> build)
    {
        try
        {
            var chart = await build();

            if (chart is not null)
            {
                charts.Add(chart);
            }
        }
        catch (DomainException ex)
        {
            _logger.LogWarning("A query-backed chart could not be built and was skipped: {Reason}", ex.Message);
        }
    }

    /// <summary>
    /// The measure a dashboard should lead with: the numeric column with the largest total. For
    /// sales data that is revenue rather than quantity or unit price, which is the right default.
    /// </summary>
    private static ColumnProfile? SelectMeasure(DatasetProfile profile) =>
        profile.Columns
            .Where(c => c.Role == ColumnRole.Numeric && c.Numeric is { Count: > 0 })
            .MaxBy(c => Math.Abs(c.Numeric!.Sum));

    /// <summary>
    /// The grouping column: categorical, and preferably one whose every group fits on the chart.
    /// Among those, the most evenly spread wins — a column where one value holds 99% of the rows
    /// makes a one-bar chart.
    /// </summary>
    /// <remarks>
    /// Fitting comes before evenness. Twenty evenly spread products are "more informative" by
    /// entropy, but a chart that has to cut them to the top twelve is a worse default than five
    /// categories shown in full.
    /// </remarks>
    private static ColumnProfile? SelectGrouping(DatasetProfile profile) =>
        profile.Columns
            .Where(c => c.Role == ColumnRole.Categorical && c.UniqueCount is > 1 and <= MaxGroupingCardinality)
            .OrderBy(c => c.UniqueCount <= MaxGroups ? 0 : 1)
            .ThenByDescending(c => c.Categorical?.NormalisedEntropy ?? 0)
            .ThenBy(c => c.UniqueCount)
            .FirstOrDefault();

    private static double? ToDouble(object? value) => value switch
    {
        null => null,
        double d => d,
        long l => l,
        int i => i,
        decimal m => (double)m,
        _ => double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any,
            CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null
    };
}
