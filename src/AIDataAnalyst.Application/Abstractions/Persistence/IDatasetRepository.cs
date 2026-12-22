using AIDataAnalyst.Application.Common;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Abstractions.Persistence;

public interface IDatasetRepository
{
    Task<Dataset?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads a dataset with its columns, ordered by position.</summary>
    Task<Dataset?> GetWithColumnsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PagedResult<Dataset>> GetPagedAsync(
        int page,
        int pageSize,
        string? search = null,
        ProcessingStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Finds an earlier upload of byte-identical content, so the UI can point it out.</summary>
    Task<Dataset?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken = default);

    Task AddAsync(Dataset dataset, CancellationToken cancellationToken = default);

    void Update(Dataset dataset);

    void Remove(Dataset dataset);

    Task ReplaceColumnsAsync(
        Guid datasetId,
        IEnumerable<DatasetColumn> columns,
        CancellationToken cancellationToken = default);

    /// <summary>Aggregate counts for the dashboard, computed in the database rather than in memory.</summary>
    Task<DatasetStatistics> GetStatisticsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Portfolio-wide counters shown on the dashboard.</summary>
public sealed record DatasetStatistics(
    int TotalDatasets,
    int CompletedDatasets,
    int FailedDatasets,
    int ProcessingDatasets,
    long TotalRows,
    long TotalStorageBytes,
    int TotalAnalyses,
    int TotalConversations);
