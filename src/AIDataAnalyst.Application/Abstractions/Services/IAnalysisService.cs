using AIDataAnalyst.Application.Dtos.Analysis;

namespace AIDataAnalyst.Application.Abstractions.Services;

public interface IAnalysisService
{
    /// <summary>
    /// Runs a fresh analysis, or returns the stored one when <paramref name="forceRefresh"/> is
    /// false and a completed analysis already exists. Model calls are not free; repeating them for
    /// an unchanged dataset would be waste.
    /// </summary>
    Task<AnalysisDto> AnalyseAsync(
        Guid datasetId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    Task<AnalysisDto?> GetLatestAsync(Guid datasetId, CancellationToken cancellationToken = default);
}
