using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Models.Charts;

/// <summary>
/// A fully-specified, ready-to-render chart: a type from a closed enum plus already-aggregated data.
/// </summary>
/// <remarks>
/// The backend never emits chart code, chart library configuration, or anything else executable,
/// and a language model is never in the path that produces this object. Chart selection is
/// deterministic and driven by column roles, so the frontend can render it without trusting the
/// payload as anything other than data.
/// </remarks>
public sealed class ChartDefinition
{
    /// <summary>Stable slug, unique within a dataset, so the UI can key and deep-link charts.</summary>
    public string Id { get; init; } = string.Empty;

    public ChartType Type { get; init; }

    public string Title { get; init; } = string.Empty;

    public string? Subtitle { get; init; }

    /// <summary>Why this chart was chosen, in one sentence. Shown as a caption.</summary>
    public string Rationale { get; init; } = string.Empty;

    /// <summary>Lower sorts first; used to put the most informative charts at the top.</summary>
    public int Priority { get; init; }

    public string? XAxisLabel { get; init; }

    public string? YAxisLabel { get; init; }

    /// <summary>Columns this chart was built from, for the "explain this chart" affordance.</summary>
    public IReadOnlyList<string> SourceColumns { get; init; } = Array.Empty<string>();

    public IReadOnlyList<ChartPoint> Points { get; init; } = Array.Empty<ChartPoint>();

    public IReadOnlyList<BoxPlotSeries>? BoxPlots { get; init; }

    public HeatmapData? Heatmap { get; init; }

    /// <summary>True when the underlying data was sampled to keep the payload small.</summary>
    public bool IsSampled { get; init; }
}
