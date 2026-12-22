namespace AIDataAnalyst.Application.Models.Ai;

/// <summary>
/// A structured, machine-checkable statement of what a user question is asking for.
/// </summary>
/// <remarks>
/// This is the pivot of the whole chat design. The language model is used only to turn a question
/// into one of these — it never produces a number. The plan is then validated against the real
/// schema, compiled into parameterised SQL, and executed against the dataset. The model is brought
/// back in at the end to phrase an answer around results it was handed. A model that invents a
/// column name produces a plan that fails validation; it cannot produce a wrong number, because it
/// is never asked for one.
/// </remarks>
public sealed class AnalysisPlan
{
    /// <summary>One of the values in <see cref="PlanIntents"/>.</summary>
    public string Intent { get; set; } = PlanIntents.Unsupported;

    /// <summary>Aggregate function for <see cref="PlanIntents.Aggregate"/> and <see cref="PlanIntents.TopN"/>.</summary>
    public string? Aggregation { get; set; }

    /// <summary>Column the aggregation is applied to.</summary>
    public string? TargetColumn { get; set; }

    /// <summary>Column to group by, for per-category answers.</summary>
    public string? GroupByColumn { get; set; }

    public List<PlanFilter> Filters { get; set; } = new();

    public string? OrderByColumn { get; set; }

    public bool Descending { get; set; } = true;

    public int? Limit { get; set; }

    /// <summary>Temporal column for <see cref="PlanIntents.Trend"/>.</summary>
    public string? TimeColumn { get; set; }

    /// <summary>One of: day, week, month, quarter, year.</summary>
    public string? TimeGranularity { get; set; }

    /// <summary>The planner's own one-line account of how it read the question.</summary>
    public string? Interpretation { get; set; }

    /// <summary>Set by the planner when the question cannot be answered from this dataset.</summary>
    public string? UnsupportedReason { get; set; }
}

/// <summary>The closed set of question shapes the planner is allowed to emit.</summary>
public static class PlanIntents
{
    /// <summary>A single aggregate value, optionally grouped: average revenue, revenue by region.</summary>
    public const string Aggregate = "aggregate";

    /// <summary>Ranked groups: top 10 customers by revenue.</summary>
    public const string TopN = "top_n";

    /// <summary>Row or distinct-value counts.</summary>
    public const string Count = "count";

    /// <summary>Distribution of one column.</summary>
    public const string Distribution = "distribution";

    /// <summary>Aggregate over time buckets.</summary>
    public const string Trend = "trend";

    /// <summary>Correlation between numeric columns; answered from the stored profile.</summary>
    public const string Correlation = "correlation";

    /// <summary>Outlier report; answered from the stored profile.</summary>
    public const string Outliers = "outliers";

    /// <summary>Data-quality report; answered from the stored profile.</summary>
    public const string Quality = "quality";

    /// <summary>Description of the columns; answered from the stored profile.</summary>
    public const string Schema = "schema";

    /// <summary>Sample rows matching optional filters.</summary>
    public const string Sample = "sample";

    /// <summary>The question cannot be answered from this dataset.</summary>
    public const string Unsupported = "unsupported";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Aggregate, TopN, Count, Distribution, Trend, Correlation, Outliers, Quality, Schema, Sample, Unsupported
    };

    /// <summary>Intents answered by running SQL against the sandbox rather than reading the profile.</summary>
    public static readonly IReadOnlySet<string> RequireQuery = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Aggregate, TopN, Count, Distribution, Trend, Sample
    };
}

/// <summary>A single predicate. Values stay as strings here and become SQL parameters later.</summary>
public sealed class PlanFilter
{
    public string Column { get; set; } = string.Empty;

    /// <summary>One of the values in <see cref="FilterOperators"/>.</summary>
    public string Operator { get; set; } = FilterOperators.EqualTo;

    public string? Value { get; set; }
}

public static class FilterOperators
{
    public const string EqualTo = "eq";
    public const string NotEqualTo = "ne";
    public const string GreaterThan = "gt";
    public const string GreaterThanOrEqual = "gte";
    public const string LessThan = "lt";
    public const string LessThanOrEqual = "lte";
    public const string Contains = "contains";
    public const string StartsWith = "starts_with";
    public const string IsNull = "is_null";
    public const string IsNotNull = "is_not_null";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        EqualTo, NotEqualTo, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual,
        Contains, StartsWith, IsNull, IsNotNull
    };

    /// <summary>Operators that do not take a value.</summary>
    public static readonly IReadOnlySet<string> Unary = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        IsNull, IsNotNull
    };
}

/// <summary>Aggregate functions the plan compiler knows how to emit safely.</summary>
public static class PlanAggregations
{
    public const string Average = "avg";
    public const string Sum = "sum";
    public const string Min = "min";
    public const string Max = "max";
    public const string Count = "count";
    public const string CountDistinct = "count_distinct";
    public const string Median = "median";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Average, Sum, Min, Max, Count, CountDistinct, Median
    };

    /// <summary>Aggregations that require a numeric target column.</summary>
    public static readonly IReadOnlySet<string> RequireNumeric = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Average, Sum, Median
    };
}
