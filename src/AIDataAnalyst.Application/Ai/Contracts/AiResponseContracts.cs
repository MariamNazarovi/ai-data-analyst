using System.Text.Json.Serialization;

namespace AIDataAnalyst.Application.Ai.Contracts;

/// <summary>
/// The wire shapes a model is expected to return, kept separate from the domain models it maps to.
/// </summary>
/// <remarks>
/// These types exist so that malformed model output fails at a deserialisation boundary rather than
/// halfway through building a domain object. Every property is nullable and every collection
/// defaults to empty: a response missing a section produces an analysis with that section empty,
/// not a null-reference exception in a background worker.
/// </remarks>
public sealed class AnalysisResponseContract
{
    [JsonPropertyName("executiveSummary")]
    public string? ExecutiveSummary { get; set; }

    [JsonPropertyName("keyInsights")]
    public List<InsightContract> KeyInsights { get; set; } = new();

    [JsonPropertyName("dataQualityFindings")]
    public List<InsightContract> DataQualityFindings { get; set; } = new();

    [JsonPropertyName("trends")]
    public List<TrendContract> Trends { get; set; } = new();

    [JsonPropertyName("recommendations")]
    public List<RecommendationContract> Recommendations { get; set; } = new();
}

public sealed class InsightContract
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("detail")]
    public string? Detail { get; set; }

    [JsonPropertyName("relatedColumn")]
    public string? RelatedColumn { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }
}

public sealed class TrendContract
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("detail")]
    public string? Detail { get; set; }

    [JsonPropertyName("direction")]
    public string? Direction { get; set; }

    [JsonPropertyName("relatedColumns")]
    public List<string> RelatedColumns { get; set; } = new();
}

public sealed class RecommendationContract
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("detail")]
    public string? Detail { get; set; }

    [JsonPropertyName("priority")]
    public string? Priority { get; set; }

    [JsonPropertyName("expectedImpact")]
    public string? ExpectedImpact { get; set; }
}

/// <summary>Response shape for the focused quality prompt.</summary>
public sealed class QualityResponseContract
{
    [JsonPropertyName("findings")]
    public List<InsightContract> Findings { get; set; } = new();
}

/// <summary>Response shape for the focused insight prompt.</summary>
public sealed class InsightsResponseContract
{
    [JsonPropertyName("executiveSummary")]
    public string? ExecutiveSummary { get; set; }

    [JsonPropertyName("insights")]
    public List<InsightContract> Insights { get; set; } = new();
}

/// <summary>Response shape for the focused recommendation prompt.</summary>
public sealed class RecommendationsResponseContract
{
    [JsonPropertyName("recommendations")]
    public List<RecommendationContract> Recommendations { get; set; } = new();
}

/// <summary>Response shape for the planner.</summary>
public sealed class PlanResponseContract
{
    [JsonPropertyName("intent")]
    public string? Intent { get; set; }

    [JsonPropertyName("aggregation")]
    public string? Aggregation { get; set; }

    [JsonPropertyName("targetColumn")]
    public string? TargetColumn { get; set; }

    [JsonPropertyName("groupByColumn")]
    public string? GroupByColumn { get; set; }

    [JsonPropertyName("filters")]
    public List<FilterContract> Filters { get; set; } = new();

    [JsonPropertyName("orderByColumn")]
    public string? OrderByColumn { get; set; }

    [JsonPropertyName("descending")]
    public bool? Descending { get; set; }

    [JsonPropertyName("limit")]
    public int? Limit { get; set; }

    [JsonPropertyName("timeColumn")]
    public string? TimeColumn { get; set; }

    [JsonPropertyName("timeGranularity")]
    public string? TimeGranularity { get; set; }

    [JsonPropertyName("interpretation")]
    public string? Interpretation { get; set; }

    [JsonPropertyName("unsupportedReason")]
    public string? UnsupportedReason { get; set; }
}

public sealed class FilterContract
{
    [JsonPropertyName("column")]
    public string? Column { get; set; }

    [JsonPropertyName("operator")]
    public string? Operator { get; set; }

    [JsonPropertyName("value")]
    public string? Value { get; set; }
}

/// <summary>Response shape for SQL generation.</summary>
public sealed class SqlResponseContract
{
    [JsonPropertyName("sql")]
    public string? Sql { get; set; }

    [JsonPropertyName("explanation")]
    public string? Explanation { get; set; }
}
