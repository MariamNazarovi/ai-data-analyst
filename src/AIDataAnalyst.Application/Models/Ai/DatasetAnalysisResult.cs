using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Ai;

/// <summary>
/// The narrative half of an analysis. Every field here is prose written either by the model or by
/// the deterministic fallback; <see cref="GeneratedBy"/> records which, and the UI says so.
/// </summary>
public sealed class DatasetAnalysisResult
{
    public string ExecutiveSummary { get; set; } = string.Empty;

    public IReadOnlyList<Insight> KeyInsights { get; set; } = Array.Empty<Insight>();

    public IReadOnlyList<Insight> DataQualityFindings { get; set; } = Array.Empty<Insight>();

    public IReadOnlyList<TrendFinding> Trends { get; set; } = Array.Empty<TrendFinding>();

    public IReadOnlyList<Recommendation> Recommendations { get; set; } = Array.Empty<Recommendation>();

    public InsightGenerator GeneratedBy { get; set; } = InsightGenerator.Heuristic;

    public string? Model { get; set; }

    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Set when the language model was configured but the call failed and the heuristic generator
    /// stood in. Surfaced in the UI rather than hidden.
    /// </summary>
    public string? FallbackReason { get; set; }
}

public sealed class Insight
{
    public string Title { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    /// <summary>Column the insight is about, when it is about one.</summary>
    public string? RelatedColumn { get; set; }

    /// <summary>One of: distribution, quality, relationship, outlier, coverage, general.</summary>
    public string Category { get; set; } = "general";
}

public sealed class TrendFinding
{
    public string Title { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    /// <summary>One of: increasing, decreasing, stable, seasonal, unclear.</summary>
    public string Direction { get; set; } = "unclear";

    public IReadOnlyList<string> RelatedColumns { get; set; } = Array.Empty<string>();
}

public sealed class Recommendation
{
    public string Title { get; set; } = string.Empty;

    public string Detail { get; set; } = string.Empty;

    /// <summary>One of: high, medium, low.</summary>
    public string Priority { get; set; } = "medium";

    public string? ExpectedImpact { get; set; }
}
