using System.Text.RegularExpressions;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Query;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Ai;

/// <summary>
/// Builds an analysis plan from a question using keyword matching, with no language model.
/// </summary>
/// <remarks>
/// <para>
/// Used whenever the model is unavailable, and as the safety net when a model returns an
/// unparseable plan. It handles the questions people actually ask of a spreadsheet — averages,
/// totals, counts, top-N rankings, breakdowns, trends — which covers most of a demo and all of the
/// suggested questions the UI offers.
/// </para>
/// <para>
/// It is genuinely worse than a model at ambiguous phrasing, and it does not pretend otherwise: a
/// question it cannot map produces an <c>unsupported</c> plan with an honest explanation rather
/// than a confident guess at the wrong column.
/// </para>
/// </remarks>
public sealed partial class HeuristicQuestionPlanner
{
    [GeneratedRegex(@"\b(top|first|bottom|last)\s+(\d{1,4})\b", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex TopNRegex();

    [GeneratedRegex(@"\b(\d{1,4})\s+(highest|lowest|largest|smallest|biggest|best|worst)\b", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex CountFirstRegex();

    public AnalysisPlan Plan(string question, DatasetSchema schema)
    {
        var normalised = question.Trim().ToLowerInvariant();

        // Profile-backed intents are checked first: they need no columns, and their vocabulary is
        // distinctive enough that matching them early avoids mis-parsing them as aggregations.
        var profileIntent = MatchProfileIntent(normalised);

        if (profileIntent is not null)
        {
            return new AnalysisPlan
            {
                Intent = profileIntent,
                Interpretation = DescribeProfileIntent(profileIntent)
            };
        }

        var mentioned = FindMentionedColumns(question, schema);
        var groupBy = FindGroupByColumn(normalised, schema, mentioned);
        var aggregation = MatchAggregation(normalised);
        var limit = MatchLimit(normalised);
        var descending = !ContainsAny(normalised, "lowest", "smallest", "least", "worst", "bottom", "fewest", "cheapest");

        if (ContainsAny(normalised, "over time", "trend", "by month", "by year", "by week", "monthly", "yearly",
                "per month", "per year", "growth", "change over"))
        {
            var timeColumn = mentioned.FirstOrDefault(c => c.Role == ColumnRole.Temporal)
                             ?? schema.Columns.FirstOrDefault(c => c.Role == ColumnRole.Temporal);

            if (timeColumn is not null)
            {
                var measure = mentioned.FirstOrDefault(c => c.Role == ColumnRole.Numeric);

                return new AnalysisPlan
                {
                    Intent = PlanIntents.Trend,
                    TimeColumn = timeColumn.Name,
                    TimeGranularity = MatchGranularity(normalised),
                    TargetColumn = measure?.Name,
                    Aggregation = measure is null ? PlanAggregations.Count : aggregation ?? PlanAggregations.Sum,
                    Interpretation = measure is null
                        ? $"Counting rows over time using {timeColumn.Name}."
                        : $"Totalling {measure.Name} over time using {timeColumn.Name}.",
                    Descending = false
                };
            }
        }

        if (ContainsAny(normalised, "how many", "count", "number of", "how much data", "total rows", "row count"))
        {
            var distinctTarget = mentioned.FirstOrDefault(c => c.Role is ColumnRole.Categorical or ColumnRole.Identifier);
            var wantsDistinct = ContainsAny(normalised, "distinct", "unique", "different");

            if (wantsDistinct && distinctTarget is not null)
            {
                return new AnalysisPlan
                {
                    Intent = PlanIntents.Count,
                    Aggregation = PlanAggregations.CountDistinct,
                    TargetColumn = distinctTarget.Name,
                    GroupByColumn = groupBy?.Name,
                    Interpretation = $"Counting distinct values of {distinctTarget.Name}."
                };
            }

            return new AnalysisPlan
            {
                Intent = PlanIntents.Count,
                GroupByColumn = groupBy?.Name,
                Limit = limit,
                Interpretation = groupBy is null
                    ? "Counting all rows in the dataset."
                    : $"Counting rows for each {groupBy.Name}."
            };
        }

        if (ContainsAny(normalised, "distribution", "breakdown", "split by", "spread of", "how are", "frequency"))
        {
            var target = mentioned.FirstOrDefault(c => c.Role is ColumnRole.Categorical or ColumnRole.Boolean)
                         ?? groupBy
                         ?? mentioned.FirstOrDefault();

            if (target is not null)
            {
                return new AnalysisPlan
                {
                    Intent = PlanIntents.Distribution,
                    TargetColumn = target.Name,
                    Limit = limit,
                    Interpretation = $"Showing how rows are distributed across {target.Name}."
                };
            }
        }

        if (ContainsAny(normalised, "show me", "list", "examples", "sample rows", "some rows", "first rows"))
        {
            return new AnalysisPlan
            {
                Intent = PlanIntents.Sample,
                Limit = limit ?? 20,
                OrderByColumn = mentioned.FirstOrDefault(c => c.Role == ColumnRole.Numeric)?.Name,
                Descending = descending,
                Interpretation = "Showing a sample of rows from the dataset."
            };
        }

        var numericTarget = mentioned.FirstOrDefault(c => c.Role == ColumnRole.Numeric && c != groupBy);

        // A ranking question: "top 10 customers by revenue", "which region sells the most".
        var isRanking = limit is not null
                        || ContainsAny(normalised, "top", "highest", "lowest", "best", "worst", "most", "least",
                            "largest", "smallest", "rank", "leading", "which ");

        if (isRanking && groupBy is not null && numericTarget is not null)
        {
            return new AnalysisPlan
            {
                Intent = PlanIntents.TopN,
                Aggregation = aggregation ?? PlanAggregations.Sum,
                TargetColumn = numericTarget.Name,
                GroupByColumn = groupBy.Name,
                Limit = limit ?? 10,
                Descending = descending,
                Interpretation =
                    $"Ranking {groupBy.Name} by {DescribeAggregation(aggregation ?? PlanAggregations.Sum)} of " +
                    $"{numericTarget.Name}, {(descending ? "highest" : "lowest")} first."
            };
        }

        if (numericTarget is not null)
        {
            var chosen = aggregation ?? (isRanking
                ? descending ? PlanAggregations.Max : PlanAggregations.Min
                : PlanAggregations.Average);

            return new AnalysisPlan
            {
                Intent = PlanIntents.Aggregate,
                Aggregation = chosen,
                TargetColumn = numericTarget.Name,
                GroupByColumn = groupBy?.Name,
                Limit = limit,
                Descending = descending,
                Interpretation = groupBy is null
                    ? $"Calculating the {DescribeAggregation(chosen)} of {numericTarget.Name}."
                    : $"Calculating the {DescribeAggregation(chosen)} of {numericTarget.Name} for each {groupBy.Name}."
            };
        }

        if (groupBy is not null)
        {
            return new AnalysisPlan
            {
                Intent = PlanIntents.Distribution,
                TargetColumn = groupBy.Name,
                Limit = limit,
                Interpretation = $"Showing how rows are distributed across {groupBy.Name}."
            };
        }

        return new AnalysisPlan
        {
            Intent = PlanIntents.Unsupported,
            UnsupportedReason =
                "I could not work out which column that question is about. Try naming a column directly, for " +
                $"example: \"average {schema.Columns.FirstOrDefault(c => c.Role == ColumnRole.Numeric)?.Name ?? "value"}\".",
            Interpretation = "The question could not be matched to a column in this dataset."
        };
    }

    private static string? MatchProfileIntent(string question)
    {
        if (ContainsAny(question, "correlat", "related", "relationship between", "linked", "associat"))
        {
            return PlanIntents.Correlation;
        }

        if (ContainsAny(question, "outlier", "anomal", "unusual", "extreme value", "strange value", "weird value"))
        {
            return PlanIntents.Outliers;
        }

        if (ContainsAny(question, "data quality", "quality problem", "quality issue", "missing value", "duplicate",
                "clean", "problems with", "issues with", "incomplete"))
        {
            return PlanIntents.Quality;
        }

        if (ContainsAny(question, "what columns", "which columns", "what fields", "what does this dataset contain",
                "describe the dataset", "what is in this", "schema", "column names"))
        {
            return PlanIntents.Schema;
        }

        if (ContainsAny(question, "most important insight", "key insight", "summarise", "summarize", "overview",
                "tell me about", "what should i know"))
        {
            return PlanIntents.Schema;
        }

        return null;
    }

    private static string DescribeProfileIntent(string intent) => intent switch
    {
        PlanIntents.Correlation => "Reviewing the correlations computed between numeric columns.",
        PlanIntents.Outliers => "Reviewing the outliers detected in numeric columns.",
        PlanIntents.Quality => "Reviewing the data quality checks for this dataset.",
        _ => "Describing the columns in this dataset."
    };

    /// <summary>
    /// Finds schema columns named in the question, preferring longer names so that a mention of
    /// "unit price" is not matched as "price" when both columns exist.
    /// </summary>
    private static IReadOnlyList<SchemaColumn> FindMentionedColumns(string question, DatasetSchema schema)
    {
        var lowered = question.ToLowerInvariant();

        return schema.Columns
            .Where(c => MentionsColumn(lowered, c))
            .OrderByDescending(c => c.Name.Length)
            .ToArray();
    }

    private static bool MentionsColumn(string loweredQuestion, SchemaColumn column)
    {
        foreach (var candidate in new[] { column.Name, column.SqlName, column.SqlName.Replace('_', ' ') })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var needle = candidate.ToLowerInvariant();

            if (needle.Length < 3)
            {
                // Very short names would match inside unrelated words; require an exact token.
                if (loweredQuestion.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(t => t.Trim('?', '.', ',', '!').Equals(needle, StringComparison.Ordinal)))
                {
                    return true;
                }

                continue;
            }

            if (loweredQuestion.Contains(needle, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Identifies the grouping column. An explicit "by X" wins; otherwise the first mentioned
    /// column that can sensibly be grouped is used.
    /// </summary>
    private static SchemaColumn? FindGroupByColumn(
        string normalisedQuestion,
        DatasetSchema schema,
        IReadOnlyList<SchemaColumn> mentioned)
    {
        var byIndex = normalisedQuestion.IndexOf(" by ", StringComparison.Ordinal);

        if (byIndex >= 0)
        {
            var tail = normalisedQuestion[(byIndex + 4)..];

            var explicitMatch = schema.Columns
                .Where(c => c.IsGroupable)
                .Where(c => tail.Contains(c.Name.ToLowerInvariant(), StringComparison.Ordinal)
                            || tail.Contains(c.SqlName.Replace('_', ' '), StringComparison.Ordinal))
                .MaxBy(c => c.Name.Length);

            if (explicitMatch is not null)
            {
                return explicitMatch;
            }
        }

        return mentioned.FirstOrDefault(c => c.Role is ColumnRole.Categorical or ColumnRole.Boolean);
    }

    private static string? MatchAggregation(string question)
    {
        if (ContainsAny(question, "average", "avg", "mean "))
        {
            return PlanAggregations.Average;
        }

        if (ContainsAny(question, "median", "typical"))
        {
            return PlanAggregations.Median;
        }

        if (ContainsAny(question, "total", "sum of", "sum ", "how much", "combined", "altogether"))
        {
            return PlanAggregations.Sum;
        }

        if (ContainsAny(question, "maximum", "max ", "highest", "largest", "biggest", "peak"))
        {
            return PlanAggregations.Max;
        }

        if (ContainsAny(question, "minimum", "min ", "lowest", "smallest", "cheapest"))
        {
            return PlanAggregations.Min;
        }

        return null;
    }

    private static int? MatchLimit(string question)
    {
        var match = TopNRegex().Match(question);

        if (match.Success && int.TryParse(match.Groups[2].Value, out var value))
        {
            return value;
        }

        match = CountFirstRegex().Match(question);

        return match.Success && int.TryParse(match.Groups[1].Value, out var alternative) ? alternative : null;
    }

    private static string MatchGranularity(string question)
    {
        if (ContainsAny(question, "by day", "daily", "per day"))
        {
            return "day";
        }

        if (ContainsAny(question, "by week", "weekly", "per week"))
        {
            return "week";
        }

        if (ContainsAny(question, "by quarter", "quarterly", "per quarter"))
        {
            return "quarter";
        }

        if (ContainsAny(question, "by year", "yearly", "annual", "per year"))
        {
            return "year";
        }

        return "month";
    }

    private static string DescribeAggregation(string aggregation) => aggregation switch
    {
        PlanAggregations.Sum => "total",
        PlanAggregations.Min => "minimum",
        PlanAggregations.Max => "maximum",
        PlanAggregations.Median => "median",
        PlanAggregations.Count => "count",
        PlanAggregations.CountDistinct => "distinct count",
        _ => "average"
    };

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.Ordinal));
}
