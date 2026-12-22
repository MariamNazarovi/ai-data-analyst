using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Profiling;

/// <summary>
/// A detected data-quality problem together with a suggested remedy.
/// </summary>
/// <remarks>
/// Suggestions are advisory. The platform never rewrites the uploaded file — the user keeps their
/// original data and decides what to do about it in their own pipeline.
/// </remarks>
public sealed class DataQualityIssue
{
    /// <summary>Stable machine-readable code, for example <c>missing_values</c> or <c>duplicate_rows</c>.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Column the issue applies to, or <c>null</c> for table-level issues.</summary>
    public string? ColumnName { get; init; }

    public DataQualitySeverity Severity { get; init; } = DataQualitySeverity.Info;

    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    /// <summary>Concrete next step, phrased as a suggestion rather than an instruction.</summary>
    public string SuggestedFix { get; init; } = string.Empty;

    public int AffectedCount { get; init; }

    public double AffectedPercentage { get; init; }

    /// <summary>Up to a few offending values, to make the issue tangible.</summary>
    public IReadOnlyList<string> ExampleValues { get; init; } = Array.Empty<string>();
}
