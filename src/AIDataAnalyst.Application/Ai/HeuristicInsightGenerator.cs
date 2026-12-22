using System.Globalization;
using System.Text;
using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.DataProcessing.Statistics;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Writes the analysis narrative from the profile alone, with no language model involved.
/// </summary>
/// <remarks>
/// <para>
/// This is not a placeholder. It is the reason the application is fully usable with no API key, and
/// the floor under every AI feature: when the model is unconfigured, unreachable, rate-limited, or
/// returns something unparseable, the user still gets a real analysis of their data rather than an
/// error page.
/// </para>
/// <para>
/// It is also the honest baseline. Everything here is a template filled from computed statistics,
/// which means it can be checked line by line — and it makes clear what the model actually adds
/// when it is available: fluency, synthesis across findings, and domain framing, rather than the
/// numbers themselves.
/// </para>
/// </remarks>
public sealed class HeuristicInsightGenerator : IHeuristicInsightGenerator
{
    private const int MaxInsights = 8;
    private const int MaxRecommendations = 5;

    public DatasetAnalysisResult Generate(DatasetProfile profile, string fileName)
    {
        return new DatasetAnalysisResult
        {
            ExecutiveSummary = BuildExecutiveSummary(profile, fileName),
            KeyInsights = BuildInsights(profile).Take(MaxInsights).ToArray(),
            DataQualityFindings = BuildQualityFindings(profile),
            Trends = BuildTrends(profile),
            Recommendations = BuildRecommendations(profile).Take(MaxRecommendations).ToArray(),
            GeneratedBy = InsightGenerator.Heuristic,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    private static string BuildExecutiveSummary(DatasetProfile profile, string fileName)
    {
        var builder = new StringBuilder();

        builder.Append(CultureInfo.InvariantCulture, $"{fileName} contains {profile.RowCount:N0} rows ");
        builder.Append(CultureInfo.InvariantCulture, $"across {profile.ColumnCount} columns");

        var composition = DescribeComposition(profile);

        if (composition.Length > 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $" ({composition})");
        }

        builder.Append(". ");

        var period = profile.Columns.FirstOrDefault(c => c.Temporal is not null)?.Temporal;

        if (period is not null)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"Records span {period.Min:yyyy-MM-dd} to {period.Max:yyyy-MM-dd}, about {period.SpanDays:N0} days. ");
        }

        if (profile.MissingCells == 0)
        {
            builder.Append("There are no missing values. ");
        }
        else
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"{profile.MissingCells:N0} cells ({profile.MissingPercentage:0.##}%) are missing. ");
        }

        if (profile.DuplicateRowCount > 0)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"{profile.DuplicateRowCount:N0} rows ({profile.DuplicateRowPercentage:0.##}%) are exact duplicates. ");
        }

        var strongest = profile.Correlations.AllPairs.FirstOrDefault();

        if (strongest is not null && Math.Abs(strongest.Coefficient) >= 0.5)
        {
            builder.Append(CultureInfo.InvariantCulture,
                $"The strongest relationship is between {strongest.ColumnA} and {strongest.ColumnB} " +
                $"(r = {strongest.Coefficient:0.##}). ");
        }

        builder.Append(CultureInfo.InvariantCulture,
            $"Overall data quality scores {profile.QualityScore:0.#} out of 100");

        var criticalCount = profile.QualityIssues.Count(i => i.Severity == DataQualitySeverity.Critical);

        builder.Append(criticalCount > 0
            ? FormattableString.Invariant($", with {criticalCount} issue(s) needing attention before analysis.")
            : ".");

        return builder.ToString();
    }

    private static string DescribeComposition(DatasetProfile profile)
    {
        var parts = new List<string>(4);

        if (profile.NumericColumnCount > 0)
        {
            parts.Add(FormattableString.Invariant($"{profile.NumericColumnCount} numeric"));
        }

        if (profile.CategoricalColumnCount > 0)
        {
            parts.Add(FormattableString.Invariant($"{profile.CategoricalColumnCount} categorical"));
        }

        if (profile.TemporalColumnCount > 0)
        {
            parts.Add(FormattableString.Invariant($"{profile.TemporalColumnCount} date"));
        }

        if (profile.TextColumnCount + profile.IdentifierColumnCount > 0)
        {
            parts.Add(FormattableString.Invariant($"{profile.TextColumnCount + profile.IdentifierColumnCount} text"));
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Builds insights in priority order, so that truncating the list keeps the most informative
    /// ones rather than whichever happened to be generated first.
    /// </summary>
    private static IEnumerable<Insight> BuildInsights(DatasetProfile profile)
    {
        var insights = new List<(int Priority, Insight Insight)>();

        AddCorrelationInsight(insights, profile);
        AddConcentrationInsight(insights, profile);
        AddSkewInsight(insights, profile);
        AddVariabilityInsight(insights, profile);
        AddOutlierInsight(insights, profile);
        AddMissingDataInsight(insights, profile);
        AddTemporalInsight(insights, profile);
        AddCardinalityInsight(insights, profile);
        AddScaleInsight(insights, profile);

        return insights.OrderBy(i => i.Priority).Select(i => i.Insight);
    }

    private static void AddCorrelationInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var strongest = profile.Correlations.AllPairs.FirstOrDefault(p => Math.Abs(p.Coefficient) >= 0.5);

        if (strongest is null)
        {
            return;
        }

        insights.Add((10, new Insight
        {
            Title = $"{strongest.ColumnA} and {strongest.ColumnB} move together",
            Detail =
                $"These two columns have a {strongest.Strength} {strongest.Direction} correlation " +
                $"(r = {strongest.Coefficient:0.###}) over {strongest.SampleSize:N0} rows where both values are " +
                "present. This is a linear association only — it does not establish that one causes the other, and " +
                "columns derived from one another will always correlate.",
            RelatedColumn = strongest.ColumnA,
            Category = "relationship"
        }));
    }

    private static void AddConcentrationInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var concentrated = profile.Columns
            .Where(c => c.Role == ColumnRole.Categorical && c.Categorical is { TopValues.Count: > 1 })
            .Select(c => (Column: c, Top: c.Categorical!.TopValues[0]))
            .Where(x => x.Top.Percentage >= 40)
            .OrderByDescending(x => x.Top.Percentage)
            .FirstOrDefault();

        if (concentrated.Column is null)
        {
            return;
        }

        insights.Add((20, new Insight
        {
            Title = $"{concentrated.Column.Name} is dominated by one value",
            Detail =
                $"'{concentrated.Top.Value}' accounts for {concentrated.Top.Percentage:0.#}% of the " +
                $"{concentrated.Column.Name} column across {concentrated.Top.Count:N0} rows, out of " +
                $"{concentrated.Column.UniqueCount:N0} distinct values. Any average computed across the whole " +
                "dataset largely describes this one group.",
            RelatedColumn = concentrated.Column.Name,
            Category = "distribution"
        }));
    }

    private static void AddSkewInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var skewed = profile.Columns
            .Where(c => c.Numeric is { Count: > 10 })
            .Where(c => Math.Abs(c.Numeric!.Skewness) >= 1)
            .OrderByDescending(c => Math.Abs(c.Numeric!.Skewness))
            .FirstOrDefault();

        if (skewed is null)
        {
            return;
        }

        var stats = skewed.Numeric!;
        var direction = stats.Skewness > 0 ? "right" : "left";
        var tail = stats.Skewness > 0 ? "high" : "low";

        insights.Add((30, new Insight
        {
            Title = $"{skewed.Name} is strongly {direction}-skewed",
            Detail =
                $"The mean ({Format(stats.Mean)}) sits well away from the median ({Format(stats.Median)}), with a " +
                $"skewness of {stats.Skewness:0.##}. A long {tail} tail is pulling the average, so the median is the " +
                "better summary of a typical value here.",
            RelatedColumn = skewed.Name,
            Category = "distribution"
        }));
    }

    private static void AddVariabilityInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var variable = profile.Columns
            .Where(c => c.Numeric is { Count: > 5 } && c.Numeric.CoefficientOfVariation is > 1)
            .OrderByDescending(c => c.Numeric!.CoefficientOfVariation)
            .FirstOrDefault();

        if (variable is null)
        {
            return;
        }

        var stats = variable.Numeric!;

        insights.Add((40, new Insight
        {
            Title = $"{variable.Name} varies widely",
            Detail =
                $"Values range from {Format(stats.Min)} to {Format(stats.Max)} with a standard deviation of " +
                $"{Format(stats.StandardDeviation)} against a mean of {Format(stats.Mean)} — the spread exceeds the " +
                "average. Segment this column before drawing conclusions from an overall figure.",
            RelatedColumn = variable.Name,
            Category = "distribution"
        }));
    }

    private static void AddOutlierInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var worst = profile.Outliers
            .Where(o => o.IqrOutlierCount > 0)
            .OrderByDescending(o => o.IqrOutlierPercentage)
            .FirstOrDefault();

        if (worst is null)
        {
            return;
        }

        var examples = worst.ExampleValues.Take(3).Select(Format).ToArray();

        insights.Add((50, new Insight
        {
            Title = $"{worst.ColumnName} contains {worst.IqrOutlierCount:N0} extreme values",
            Detail =
                $"{worst.IqrOutlierPercentage:0.##}% of values fall outside the interquartile fences " +
                $"[{Format(worst.LowerFence)}, {Format(worst.UpperFence)}]" +
                (examples.Length > 0 ? $", for example {string.Join(", ", examples)}" : string.Empty) +
                $". The z-score test at {worst.ZScoreThreshold:0.#} flags {worst.ZScoreOutlierCount:N0}. " +
                "Extreme values are often the most interesting rows, so check them before excluding any.",
            RelatedColumn = worst.ColumnName,
            Category = "outlier"
        }));
    }

    private static void AddMissingDataInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var worst = profile.Columns
            .Where(c => c.MissingPercentage >= 5)
            .OrderByDescending(c => c.MissingPercentage)
            .FirstOrDefault();

        if (worst is null)
        {
            return;
        }

        var alsoAffected = profile.Columns.Count(c => c.MissingPercentage >= 5) - 1;

        insights.Add((25, new Insight
        {
            Title = $"{worst.Name} is {worst.MissingPercentage:0.#}% empty",
            Detail =
                $"{worst.MissingCount:N0} of {worst.TotalCount:N0} values are missing" +
                (alsoAffected > 0
                    ? $", and {alsoAffected} other column(s) are missing at least 5% of their values"
                    : string.Empty) +
                ". Any analysis using this column silently drops those rows, which can bias the result if the gaps " +
                "are not random.",
            RelatedColumn = worst.Name,
            Category = "coverage"
        }));
    }

    private static void AddTemporalInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var temporal = profile.Columns.FirstOrDefault(c => c.Temporal is { Timeline.Count: > 2 });

        if (temporal?.Temporal is null)
        {
            return;
        }

        var stats = temporal.Temporal;
        var counts = stats.Timeline.Select(b => (double)b.Count).ToArray();
        var direction = TemporalAnalyzer.DescribeDirection(counts);
        var busiest = stats.Timeline.MaxBy(b => b.Count)!;
        var quietest = stats.Timeline.MinBy(b => b.Count)!;

        insights.Add((35, new Insight
        {
            Title = $"Coverage by {temporal.Name} is {direction}",
            Detail =
                $"Grouped by {stats.Granularity}, record volume runs from {quietest.Count:N0} in {quietest.Label} " +
                $"to {busiest.Count:N0} in {busiest.Label} across {stats.Timeline.Count} periods. " +
                "This describes how many rows fall in each period, not a trend in any measure.",
            RelatedColumn = temporal.Name,
            Category = "coverage"
        }));
    }

    private static void AddCardinalityInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var constant = profile.Columns.Where(c => c.UniqueCount == 1 && c.MissingCount < c.TotalCount).ToArray();

        if (constant.Length == 0)
        {
            return;
        }

        insights.Add((60, new Insight
        {
            Title = constant.Length == 1
                ? $"{constant[0].Name} never changes"
                : $"{constant.Length} columns never change",
            Detail =
                $"{string.Join(", ", constant.Take(5).Select(c => c.Name))} " +
                $"{(constant.Length == 1 ? "holds" : "each hold")} a single value for every row, so " +
                $"{(constant.Length == 1 ? "it contributes" : "they contribute")} nothing to grouping, correlation " +
                "or modelling.",
            RelatedColumn = constant[0].Name,
            Category = "general"
        }));
    }

    private static void AddScaleInsight(List<(int, Insight)> insights, DatasetProfile profile)
    {
        var numeric = profile.Columns.Where(c => c.Numeric is { Count: > 0 }).ToArray();

        if (numeric.Length < 2)
        {
            return;
        }

        var largest = numeric.MaxBy(c => Math.Abs(c.Numeric!.Mean))!;
        var smallest = numeric.MinBy(c => Math.Abs(c.Numeric!.Mean))!;

        var largestMean = Math.Abs(largest.Numeric!.Mean);
        var smallestMean = Math.Abs(smallest.Numeric!.Mean);

        if (smallestMean < double.Epsilon || largestMean / smallestMean < 1000)
        {
            return;
        }

        insights.Add((70, new Insight
        {
            Title = "Numeric columns span very different scales",
            Detail =
                $"{largest.Name} averages {Format(largest.Numeric.Mean)} while {smallest.Name} averages " +
                $"{Format(smallest.Numeric.Mean)} — several orders of magnitude apart. Any distance-based method " +
                "will be dominated by the larger column unless the features are scaled first.",
            Category = "general"
        }));
    }

    /// <summary>
    /// Turns the computed quality issues into narrative findings, preserving the ordering the
    /// analyzer already applied by severity.
    /// </summary>
    private static IReadOnlyList<Insight> BuildQualityFindings(DatasetProfile profile)
    {
        if (profile.QualityIssues.Count == 0)
        {
            return new[]
            {
                new Insight
                {
                    Title = "No data quality problems detected",
                    Detail =
                        "No missing values, duplicate rows, type inconsistencies or inconsistent categories were " +
                        "found. The checks cover completeness, uniqueness, type consistency and outliers — they do " +
                        "not verify that the values are correct.",
                    Category = "quality"
                }
            };
        }

        return profile.QualityIssues
            .Take(8)
            .Select(issue => new Insight
            {
                Title = issue.Title,
                Detail = $"{issue.Description} {issue.SuggestedFix}",
                RelatedColumn = issue.ColumnName,
                Category = "quality"
            })
            .ToArray();
    }

    private static IReadOnlyList<TrendFinding> BuildTrends(DatasetProfile profile)
    {
        var temporalColumns = profile.Columns
            .Where(c => c.Temporal is { Timeline.Count: > 3 })
            .Take(2)
            .ToArray();

        if (temporalColumns.Length == 0)
        {
            return Array.Empty<TrendFinding>();
        }

        return temporalColumns.Select(column =>
        {
            var stats = column.Temporal!;
            var counts = stats.Timeline.Select(b => (double)b.Count).ToArray();
            var direction = TemporalAnalyzer.DescribeDirection(counts);
            var first = stats.Timeline[0];
            var last = stats.Timeline[^1];

            return new TrendFinding
            {
                Title = $"Record volume by {column.Name} is {direction}",
                Detail =
                    $"Row counts move from {first.Count:N0} in {first.Label} to {last.Count:N0} in {last.Label}, " +
                    $"grouped by {stats.Granularity}. This compares the start and end of the series and is a " +
                    "description of coverage, not a statistical trend test.",
                Direction = direction,
                RelatedColumns = new[] { column.Name }
            };
        }).ToArray();
    }

    private static IEnumerable<Recommendation> BuildRecommendations(DatasetProfile profile)
    {
        var recommendations = new List<(int Priority, Recommendation Recommendation)>();

        foreach (var issue in profile.QualityIssues
                     .Where(i => i.Severity >= DataQualitySeverity.Warning)
                     .Take(3))
        {
            recommendations.Add((issue.Severity == DataQualitySeverity.Critical ? 1 : 2, new Recommendation
            {
                Title = $"Address {issue.Title.ToLowerInvariant()}",
                Detail = issue.SuggestedFix,
                Priority = issue.Severity == DataQualitySeverity.Critical ? "high" : "medium",
                ExpectedImpact = issue.AffectedPercentage > 0
                    ? FormattableString.Invariant($"Affects {issue.AffectedPercentage:0.##}% of the relevant values.")
                    : null
            }));
        }

        var strongest = profile.Correlations.AllPairs.FirstOrDefault(p => Math.Abs(p.Coefficient) >= 0.6);

        if (strongest is not null)
        {
            recommendations.Add((3, new Recommendation
            {
                Title = $"Investigate the link between {strongest.ColumnA} and {strongest.ColumnB}",
                Detail =
                    $"These columns correlate at r = {strongest.Coefficient:0.###}. Check whether one is derived " +
                    "from the other, whether a third factor explains both, and whether keeping both would introduce " +
                    "collinearity into a model.",
                Priority = "medium",
                ExpectedImpact = "Clarifies whether the relationship is informative or an artefact."
            }));
        }

        var groupable = profile.Columns.FirstOrDefault(c =>
            c.Role == ColumnRole.Categorical && c.UniqueCount is > 1 and <= 20);

        var measure = profile.Columns.FirstOrDefault(c => c.Role == ColumnRole.Numeric);

        if (groupable is not null && measure is not null)
        {
            recommendations.Add((4, new Recommendation
            {
                Title = $"Compare {measure.Name} across {groupable.Name}",
                Detail =
                    $"{groupable.Name} has {groupable.UniqueCount} distinct values, which is a workable number of " +
                    $"groups. Segmenting {measure.Name} by it will show whether the overall average hides " +
                    "meaningfully different groups.",
                Priority = "medium",
                ExpectedImpact = "Turns a single headline figure into a comparison you can act on."
            }));
        }

        var temporal = profile.Columns.FirstOrDefault(c => c.Role == ColumnRole.Temporal);

        if (temporal is not null && measure is not null)
        {
            recommendations.Add((5, new Recommendation
            {
                Title = $"Track {measure.Name} over {temporal.Name}",
                Detail =
                    $"With a date column covering {temporal.Temporal?.SpanDays:N0} days, plotting {measure.Name} " +
                    "over time will show whether it is moving, and whether any seasonality needs accounting for " +
                    "before comparing periods.",
                Priority = "low",
                ExpectedImpact = "Separates genuine change from period-to-period noise."
            }));
        }

        if (recommendations.Count == 0)
        {
            recommendations.Add((9, new Recommendation
            {
                Title = "Define the question this dataset should answer",
                Detail =
                    "The data is structurally sound and no quality issues stand out. The most useful next step is " +
                    "to state the decision it needs to support, which determines which columns matter and which " +
                    "comparisons are worth making.",
                Priority = "medium"
            }));
        }

        return recommendations.OrderBy(r => r.Priority).Select(r => r.Recommendation);
    }

    private static string Format(double value)
    {
        var magnitude = Math.Abs(value);

        return magnitude switch
        {
            >= 1_000_000 => value.ToString("N0", CultureInfo.InvariantCulture),
            >= 1_000 => value.ToString("N1", CultureInfo.InvariantCulture),
            >= 1 => value.ToString("0.##", CultureInfo.InvariantCulture),
            _ => value.ToString("0.####", CultureInfo.InvariantCulture)
        };
    }
}
