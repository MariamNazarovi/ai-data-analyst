using AIDataAnalyst.Application.Common;
using AIDataAnalyst.Application.Dtos.Datasets;
using AIDataAnalyst.Domain.Enums;

namespace AIDataAnalyst.Application.Abstractions.Services;

/// <summary>
/// The dataset use cases. Controllers call these and do nothing else; all orchestration,
/// validation and mapping happens here.
/// </summary>
public interface IDatasetService
{
    /// <summary>
    /// Validates and stores an upload, then queues profiling. Returns as soon as the file is safely
    /// on disk, so a large file does not hold the request open.
    /// </summary>
    Task<DatasetDetailDto> UploadAsync(
        DatasetUploadRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<DatasetSummaryDto>> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        ProcessingStatus? status,
        CancellationToken cancellationToken = default);

    Task<DatasetDetailDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<DatasetStatusDto> GetStatusAsync(Guid id, CancellationToken cancellationToken = default);

    Task<DataPreviewDto> GetPreviewAsync(
        Guid id,
        PreviewQuery query,
        CancellationToken cancellationToken = default);

    Task<DatasetProfileDto> GetProfileAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ColumnStatisticsDto> GetStatisticsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CorrelationDto> GetCorrelationsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<OutlierReportDto> GetOutliersAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ChartCollectionDto> GetChartsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default);

    /// <summary>Deletes the dataset, its stored file, its sandbox and every derived record.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
