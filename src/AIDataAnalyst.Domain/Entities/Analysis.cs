using AIDataAnalyst.Domain.Common;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Domain.Entities;

/// <summary>
/// A stored AI analysis run. Keeping the model name, generator and token counts makes cost and
/// provenance auditable after the fact.
/// </summary>
public class Analysis : EntityBase
{
    public Guid DatasetId { get; set; }

    public Dataset? Dataset { get; set; }

    public AnalysisKind Kind { get; set; } = AnalysisKind.FullAnalysis;

    public AnalysisStatus Status { get; set; } = AnalysisStatus.Pending;

    public InsightGenerator GeneratedBy { get; set; } = InsightGenerator.Heuristic;

    /// <summary>Model identifier used for the run, or <c>null</c> for the heuristic generator.</summary>
    public string? Model { get; set; }

    public string? ExecutiveSummary { get; set; }

    /// <summary>Serialised analysis result. Stored as <c>jsonb</c> on PostgreSQL.</summary>
    public string? PayloadJson { get; set; }

    public string? ErrorMessage { get; set; }

    public long DurationMs { get; set; }

    public int PromptTokens { get; set; }

    public int CompletionTokens { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}
