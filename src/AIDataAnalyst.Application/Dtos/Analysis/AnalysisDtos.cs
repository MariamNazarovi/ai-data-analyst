namespace AIDataAnalyst.Application.Dtos.Analysis;

/// <summary>An AI analysis as returned to the client.</summary>
public sealed class AnalysisDto
{
    public Guid Id { get; init; }

    public Guid DatasetId { get; init; }

    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// <c>LanguageModel</c> or <c>Heuristic</c>. The UI shows this so the reader always knows
    /// whether they are looking at model output.
    /// </summary>
    public string GeneratedBy { get; init; } = string.Empty;

    public string? Model { get; init; }

    public string ExecutiveSummary { get; init; } = string.Empty;

    public IReadOnlyList<InsightDto> KeyInsights { get; init; } = Array.Empty<InsightDto>();

    public IReadOnlyList<InsightDto> DataQuality { get; init; } = Array.Empty<InsightDto>();

    public IReadOnlyList<TrendDto> Trends { get; init; } = Array.Empty<TrendDto>();

    public IReadOnlyList<RecommendationDto> Recommendations { get; init; } = Array.Empty<RecommendationDto>();

    public DateTimeOffset CreatedAt { get; init; }

    public long DurationMs { get; init; }

    public int PromptTokens { get; init; }

    public int CompletionTokens { get; init; }

    /// <summary>Set when a model was configured but the deterministic generator produced this result.</summary>
    public string? FallbackReason { get; init; }
}

public sealed class InsightDto
{
    public string Title { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public string? RelatedColumn { get; init; }

    public string Category { get; init; } = string.Empty;
}

public sealed class TrendDto
{
    public string Title { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public string Direction { get; init; } = string.Empty;

    public IReadOnlyList<string> RelatedColumns { get; init; } = Array.Empty<string>();
}

public sealed class RecommendationDto
{
    public string Title { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public string Priority { get; init; } = string.Empty;

    public string? ExpectedImpact { get; init; }
}

/// <summary>Body of the analyse request.</summary>
public sealed class AnalyseRequestDto
{
    /// <summary>Re-run even if a completed analysis exists. Defaults to false to avoid needless model calls.</summary>
    public bool ForceRefresh { get; init; }
}
