using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Application.Models.Profiling;

namespace AIDataAnalyst.Application.Abstractions.Ai;

/// <summary>
/// Produces the narrative analysis of a profiled dataset.
/// </summary>
/// <remarks>
/// Implementations must degrade rather than fail: if no model is configured, or the call fails, or
/// the response does not parse, the deterministic generator produces the analysis instead and the
/// result records that it did.
/// </remarks>
public interface IAiAnalysisService
{
    Task<DatasetAnalysisResult> AnalyseAsync(
        DatasetProfile profile,
        string fileName,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The deterministic analysis path: readable findings computed straight from the profile.
/// </summary>
/// <remarks>
/// This is not a stub. It is what makes the application demonstrable with no API key at all, and it
/// is the floor under every AI feature — when the model is unavailable the user still gets a real
/// analysis, just a plainer one.
/// </remarks>
public interface IHeuristicInsightGenerator
{
    DatasetAnalysisResult Generate(DatasetProfile profile, string fileName);
}
