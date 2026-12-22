using System.Globalization;
using System.Text.Json;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Reporting;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Dtos.Reports;
using AIDataAnalyst.Application.Models.Ai;
using AIDataAnalyst.Domain.Entities;
using AIDataAnalyst.Domain.Enums;
using AIDataAnalyst.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace AIDataAnalyst.Application.Services;

/// <summary>
/// Generates, stores and serves analysis reports.
/// </summary>
public sealed class ReportService : IReportService
{
    private const string PdfContentType = "application/pdf";

    private readonly IReportRepository _reports;
    private readonly IAnalysisRepository _analyses;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDatasetProfileReader _profiles;
    private readonly IChartService _charts;
    private readonly IReportGenerator _generator;
    private readonly IAnalysisService _analysisService;
    private readonly IFileStorage _storage;
    private readonly ILogger<ReportService> _logger;

    public ReportService(
        IReportRepository reports,
        IAnalysisRepository analyses,
        IUnitOfWork unitOfWork,
        IDatasetProfileReader profiles,
        IChartService charts,
        IReportGenerator generator,
        IAnalysisService analysisService,
        IFileStorage storage,
        ILogger<ReportService> logger)
    {
        _reports = reports;
        _analyses = analyses;
        _unitOfWork = unitOfWork;
        _profiles = profiles;
        _charts = charts;
        _generator = generator;
        _analysisService = analysisService;
        _storage = storage;
        _logger = logger;
    }

    public async Task<ReportDto> GenerateAsync(
        Guid datasetId,
        ReportRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var (dataset, profile) = await _profiles.GetDatasetWithProfileAsync(datasetId, cancellationToken);

        DatasetAnalysisResult? analysisResult = null;
        Guid? analysisId = null;

        if (request.IncludeAiInsights)
        {
            // Runs an analysis if none exists yet, so a first-time report is complete rather than
            // quietly missing its narrative sections.
            var analysis = await _analyses.GetLatestAsync(datasetId, AnalysisKind.FullAnalysis, cancellationToken);

            if (analysis is not { Status: AnalysisStatus.Completed })
            {
                await _analysisService.AnalyseAsync(datasetId, forceRefresh: false, cancellationToken);
                analysis = await _analyses.GetLatestAsync(datasetId, AnalysisKind.FullAnalysis, cancellationToken);
            }

            if (analysis is not null)
            {
                analysisId = analysis.Id;
                analysisResult = DeserialiseAnalysis(analysis.PayloadJson);
            }
        }

        var charts = request.IncludeCharts
            ? await _charts.GetChartsAsync(datasetId, profile, cancellationToken)
            : Array.Empty<Models.Charts.ChartDefinition>();

        var context = new ReportContext
        {
            Dataset = dataset,
            Profile = profile,
            Analysis = analysisResult,
            Charts = charts,
            GeneratedAt = DateTimeOffset.UtcNow
        };

        var bytes = await _generator.GenerateAsync(context, cancellationToken);

        var fileName = BuildFileName(dataset);

        using var stream = new MemoryStream(bytes);
        var storedName = await _storage.SaveAsync(datasetId, fileName, stream, cancellationToken);

        var report = new AnalysisReport
        {
            DatasetId = datasetId,
            Format = ReportFormat.Pdf,
            StoredFileName = storedName,
            SizeBytes = bytes.LongLength,
            GeneratedAt = context.GeneratedAt,
            AnalysisId = analysisId
        };

        await _reports.AddAsync(report, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Generated report {ReportId} for dataset {DatasetId} ({SizeBytes} bytes).",
            report.Id,
            datasetId,
            report.SizeBytes);

        return ToDto(report);
    }

    public async Task<ReportDownload> GetLatestAsync(Guid datasetId, CancellationToken cancellationToken = default)
    {
        var report = await _reports.GetLatestForDatasetAsync(datasetId, cancellationToken);

        if (report is null)
        {
            // Downloading before generating is a reasonable thing for a user to try; produce the
            // report rather than telling them to press a different button first.
            await GenerateAsync(datasetId, new ReportRequestDto(), cancellationToken);
            report = await _reports.GetLatestForDatasetAsync(datasetId, cancellationToken);
        }

        if (report is null)
        {
            throw new NotFoundException($"No report is available for dataset '{datasetId}'.");
        }

        var stream = await _storage.OpenReadAsync(datasetId, report.StoredFileName, cancellationToken);

        return new ReportDownload(stream, report.StoredFileName, PdfContentType);
    }

    private static string BuildFileName(Dataset dataset)
    {
        var stem = Path.GetFileNameWithoutExtension(dataset.StoredFileName);
        var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        return $"report-{stem}-{timestamp}.pdf";
    }

    private static ReportDto ToDto(AnalysisReport report) => new()
    {
        Id = report.Id,
        DatasetId = report.DatasetId,
        Format = report.Format.ToString().ToUpperInvariant(),
        FileName = report.StoredFileName,
        SizeBytes = report.SizeBytes,
        GeneratedAt = report.GeneratedAt,
        DownloadUrl = $"/api/datasets/{report.DatasetId}/report"
    };

    private static DatasetAnalysisResult? DeserialiseAnalysis(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<DatasetAnalysisResult>(
                payloadJson,
                DatasetProfileReader.SerializerOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
