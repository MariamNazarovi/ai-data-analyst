using AIDataAnalyst.Domain.Entities;

namespace AIDataAnalyst.Application.Abstractions.Persistence;

public interface IReportRepository
{
    Task<AnalysisReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<AnalysisReport?> GetLatestForDatasetAsync(Guid datasetId, CancellationToken cancellationToken = default);

    Task AddAsync(AnalysisReport report, CancellationToken cancellationToken = default);
}
