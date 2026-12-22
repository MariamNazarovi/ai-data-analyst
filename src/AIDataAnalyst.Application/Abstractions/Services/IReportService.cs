using AIDataAnalyst.Application.Dtos.Reports;

namespace AIDataAnalyst.Application.Abstractions.Services;

public interface IReportService
{
    Task<ReportDto> GenerateAsync(
        Guid datasetId,
        ReportRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>Opens the most recent report for download, generating one if none exists yet.</summary>
    Task<ReportDownload> GetLatestAsync(Guid datasetId, CancellationToken cancellationToken = default);
}

public sealed record ReportDownload(Stream Content, string FileName, string ContentType);
