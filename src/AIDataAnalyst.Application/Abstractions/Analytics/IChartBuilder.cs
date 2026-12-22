using AIDataAnalyst.Application.Models.Charts;
using AIDataAnalyst.Application.Models.Profiling;

namespace AIDataAnalyst.Application.Abstractions.Analytics;

/// <summary>
/// Chooses and populates the charts worth showing for a dataset, from the stored profile.
/// </summary>
/// <remarks>
/// Selection is rule-based on column roles — a numeric column gets a histogram, a categorical
/// column paired with a numeric one gets a bar chart, a temporal column gets a line chart — and
/// never involves a language model.
/// </remarks>
public interface IChartBuilder
{
    /// <summary>Charts derivable from the profile alone, ordered by usefulness.</summary>
    IReadOnlyList<ChartDefinition> BuildFromProfile(DatasetProfile profile);
}
