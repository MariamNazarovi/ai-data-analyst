using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Domain.Entities;

namespace AIDataAnalyst.Application.Abstractions.Reporting;

/// <summary>Renders a complete analysis into a downloadable document.</summary>
public interface IReportGenerator
{
    /// <summary>Produces the report bytes. The caller owns storing them and recording the metadata.</summary>
    Task<byte[]> GenerateAsync(ReportContext context, CancellationToken cancellationToken = default);
}

/// <summary>Everything a report needs, gathered by the application layer so rendering stays pure.</summary>
public sealed class ReportContext
{
    public required Dataset Dataset { get; init; }

    public required DatasetProfile Profile { get; init; }

    /// <summary>Narrative sections, or <c>null</c> to render a statistics-only report.</summary>
    public DatasetAnalysisResult? Analysis { get; init; }

    public IReadOnlyList<ChartDefinition> Charts { get; init; } = Array.Empty<ChartDefinition>();

    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
}
