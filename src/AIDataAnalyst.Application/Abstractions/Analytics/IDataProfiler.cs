using AIDataAnalyst.Application.Models.Profiling;
using AIDataAnalyst.Application.Models.Tabular;

namespace AIDataAnalyst.Application.Abstractions.Analytics;

/// <summary>
/// Turns a parsed table into a complete deterministic profile.
/// </summary>
/// <remarks>
/// Pure and synchronous by design: same input, same output, no I/O, no clock beyond a timestamp,
/// no model. That is what makes the profile trustworthy as the grounding for everything else, and
/// what makes it straightforward to test.
/// </remarks>
public interface IDataProfiler
{
    DatasetProfile Profile(TabularData data, CancellationToken cancellationToken = default);
}
