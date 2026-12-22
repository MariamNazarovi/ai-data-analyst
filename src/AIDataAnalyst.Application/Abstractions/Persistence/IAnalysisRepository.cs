using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Abstractions.Persistence;

public interface IAnalysisRepository
{
    Task<Analysis?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Most recent completed analysis of a kind, which is what the UI shows by default.</summary>
    Task<Analysis?> GetLatestAsync(Guid datasetId, AnalysisKind kind, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Analysis>> GetForDatasetAsync(Guid datasetId, CancellationToken cancellationToken = default);

    Task AddAsync(Analysis analysis, CancellationToken cancellationToken = default);

    void Update(Analysis analysis);
}
